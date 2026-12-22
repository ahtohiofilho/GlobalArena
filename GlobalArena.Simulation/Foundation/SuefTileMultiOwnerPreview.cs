using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTileMultiOwnerCase(SuefTileOccupationOption? Choice,
    IReadOnlyList<SuefMultiOwnerMarketEstimate> Goods)
{
    internal BigInteger Result(CivilizationId owner)=>Goods.Aggregate(BigInteger.Zero,
        (sum,g)=>sum+g.Finances.Single(f=>f.Owner==owner).OperatingResultScaled);
}

/// <summary>Trusted stationary next-close screen. Seller-specific native
/// paths and tariffs, one physical market price per tile, separate owner
/// accounts. No foreign occupation orders or automatic execution.</summary>
internal sealed class SuefTileMultiOwnerPreview
{
    private readonly SuefConsecutiveEconomicSession _session;
    private readonly WorldState _opening;
    internal CivilizationId Owner {get;}
    internal SuefTileMultiOwnerCase Baseline {get;}
    internal IReadOnlyList<FoundationTemporalPhysicalProduction> BaselineProduction {get;}
    internal IReadOnlyList<SuefTileMultiOwnerCase> Options {get;}
    internal IReadOnlyList<CommodityId> UnpricedOptions {get;}
    internal SuefTileMultiOwnerCase? Improvement {get;}
    internal int QuoteCount {get;}
    internal long BuyerChecks {get;}
    internal long BuyerCheckBound {get;}
    internal bool IsCurrent=>ReferenceEquals(_opening,_session.Current);

    private SuefTileMultiOwnerPreview(SuefConsecutiveEconomicSession session,WorldState opening,CivilizationId owner,
        SuefTileMultiOwnerCase baseline,SuefTileMultiOwnerCase[] options,CommodityId[] unpriced,int quotes,long checks,long bound,
        FoundationTemporalPhysicalProduction[] baselineProduction)
    {
        _session=session;_opening=opening;Owner=owner;Baseline=baseline;BaselineProduction=Array.AsReadOnly(baselineProduction);
        Options=Array.AsReadOnly(options);UnpricedOptions=Array.AsReadOnly(unpriced);
        QuoteCount=quotes;BuyerChecks=checks;BuyerCheckBound=bound;
        Improvement=options.Where(o=>o.Choice!.Orders.Count>0&&o.Result(owner)>baseline.Result(owner))
            .OrderByDescending(o=>o.Result(owner)).ThenBy(o=>o.Choice!.Item.Value).FirstOrDefault();
    }

    internal void RequireMatches(SuefConsecutiveEconomicSession session)
    {
        if(!ReferenceEquals(session,_session)||!IsCurrent)
            throw new InvalidOperationException("Foreign or stale specialization market evidence.");
    }

    internal static SuefTileMultiOwnerPreview Prepare(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,FoundationActivityCommodityDemandPolicy demand,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerId worker,int maxQuotes,long maxBuyerChecks)
    {
        var rates=paths.Read(session);var tolls=paths.ReadTolls(session);
        var opening=session.Current;var prior=session.LatestAccepted!;
        var provider=session.CurrentProvider;var primary=provider.PrimaryProduction!;
        if(!opening.Civilizations.Civilizations.Contains(owner)||prior.Maintenance is null||
            !provider.SettleExperimentalMaintenance||provider.MilitaryUnits is not null||
            provider.IndustrialWorkMoneyMicro.HasValue||provider.Electrical is not null||
            opening.Constructions.Projects.Any(p=>!p.IsActivated)||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated)||opening.EdgeTravels.Pending.Count!=0)
            throw new InvalidOperationException("Require stationary settled primary economy.");
        var people=opening.Workers.Workers.ToArray();
        if(people.Any(w=>!w.TacticalTileId.HasValue||
            w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            throw new InvalidOperationException("Require stationary residents.");
        var installed=provider.InventoryDemand is { } inventory?
            SuefInstalledDemand.Project(opening,provider,inventory).Demand:Array.Empty<FoundationPhysicalPresenceDemand>();
        if(!paths.Nodes.ToHashSet().SetEquals(people.Select(w=>w.TacticalTileId!.Value).Concat(installed.Select(r=>r.Node)))||
            !paths.Origins.ToHashSet().SetEquals(people.Select(w=>(Seller:w.Owner,Node:w.TacticalTileId!.Value))))
            throw new InvalidOperationException("Require complete physical market destinations and resident origins.");
        var items=demand.Commodities.OrderBy(i=>i.Value).ToArray();
        var remoteResidents=people.Where(w=>w.TacticalTileId!=node).ToArray();
        int remoteQuotes=checked(remoteResidents.Select(w=>(w.Owner,w.TacticalTileId)).Distinct().Count()+
            SuefTileOrdinaryAllocation.StationaryQuoteBound(remoteResidents,items.Length));
        if(maxQuotes<=remoteQuotes)throw new InvalidOperationException("Network quote budget exceeded.");
        long bound=checked(3L*items.Length*paths.Origins.Count*paths.Nodes.Count);
        if(maxBuyerChecks<bound)throw new InvalidOperationException("Network buyer-check budget exceeded.");
        // The local screen authorizes only own single-owner tiles; the
        // remote projection still handles multiple owners and shared prices.
        var local=session.PreviewTileOccupation(owner,node,worker,maxQuotes-remoteQuotes);
        var remote=SuefTileOrdinaryAllocation.Stationary(opening,primary,demand,remoteResidents,installed,
            SuefTileOrdinaryAllocation.Signals(session),out _).Where(w=>w.Activity==PhysicalWorkerActivity.Producing).ToArray();
        var stationary=remote.Select(w=>new FoundationPersistentWorkerSlice(w.Id,w.TacticalTileId!.Value,
            0U,1_000_000U,PhysicalWorkerActivity.Producing,w.Occupation!.Value,null)).ToArray();
        var remoteProduction=SuefTileProductivityProjection.Project(opening,primary,remote.ToDictionary(w=>w.Id),stationary);
        var baselineProduction=remoteProduction.Concat(local.Baseline).ToArray();
        var assigned=baselineProduction.ToDictionary(r=>r.Worker);
        var slices=people.Select(w=>assigned.TryGetValue(w.Id,out var row)?
            new FoundationWorkerTemporalNodeSlice(w.Id,w.TacticalTileId!.Value,1_000_000U,1_000_000U,
                PhysicalWorkerActivity.Producing,row.SliceOccupation):
            new FoundationWorkerTemporalNodeSlice(w.Id,w.TacticalTileId!.Value,1_000_000U,0U,
                PhysicalWorkerActivity.Other,w.Occupation!.Value)).ToArray();
        var presence=FoundationPhysicalPresenceDemographicProjector.Project(opening,slices,demand,
            retainWorkerDemand:provider.InventoryDemand is not null);
        var temporal=new FoundationTemporalEconomicTurnInputs(presence,slices,
            baselineProduction);
        var inputs=FoundationTemporalNativeMarketInputs.FromTemporal(opening,temporal,demand,installed);
        var taxes=prior.Witness.Settlement.TaxRates.ToDictionary(t=>t.Civilization,t=>t.GrossRevenueBasisPoints);
        var cargo=prior.Witness.CyclePolicy.Cargo;
        if(items.Any(i=>cargo.CargoMicro(i,1_000_000UL)==0UL||cargo.CargoMicro(i,1_000_000UL)%1_000_000UL!=0UL))
            throw new InvalidOperationException("Require integer cargo multiples.");
        long checks=0;
        var markets=new List<PreparedMarket>();
        foreach(var item in items)
        {
            var rows=inputs.DemandByCivilization.Where(d=>d.Commodity==item)
                .Select(d=>new SuefOwnerMarketDemand(d.Owner,d.Tile,d.DemandMicro)).ToArray();
            var lots=inputs.SupplyLots.Where(l=>l.Commodity==item)
                .Select(l=>new SuefOwnerMarketLot(l.Owner,l.Tile,l.CapacityMicroPerTurn)).ToArray();
            if(rows.Length==0)
            {
                if(lots.Length!=0)throw new InvalidOperationException("Supply without demand.");
                continue;
            }
            var destinations=rows.Select(r=>r.Node).ToHashSet();
            var itemRates=rates.Where(p=>destinations.Contains(p.Key.Source)&&destinations.Contains(p.Key.Target))
                .ToDictionary(p=>p.Key,p=>p.Value);
            var itemTolls=tolls.Where(p=>itemRates.ContainsKey(p.Key)).ToDictionary(p=>p.Key,p=>p.Value);
            markets.Add(new(item,rows,lots,destinations,itemRates,itemTolls,cargo.CargoMicro(item,1_000_000UL)/1_000_000UL));
        }
        SuefMultiOwnerMarketEstimate? Market(PreparedMarket m,SuefOwnerMarketLot[] lots)
        {
            if(lots.Any(l=>!m.Destinations.Contains(l.Source)))return null;
            long work=checked((long)lots.Length*m.Destinations.Count);
            var result=SuefMultiOwnerSequentialMarket.Evaluate(m.Item,m.Rows,lots,m.Rates,taxes,
                maxBuyerChecks-checks,m.Tolls,m.CargoMultiple);
            checks=checked(checks+work); // conservative even for failed arms
            return result;
        }
        var baseline=markets.Select(m=>Market(m,m.Lots)??
            throw new InvalidOperationException("Unpriced baseline market.")).ToArray();
        var options=new List<SuefTileMultiOwnerCase>();var unpriced=new List<CommodityId>();
        foreach(var option in local.Options)
        {
            ulong produced=option.Production.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro));
            if(produced>0UL&&!markets.Any(m=>m.Item==option.Item)){unpriced.Add(option.Item);continue;}
            var goods=new List<SuefMultiOwnerMarketEstimate>();
            for(int i=0;i<markets.Count;i++)
            {
                var m=markets[i];
                // Exactly one commodity per tile. The replacement lot
                // occupies the same native node/owner ordering as the
                // original adapter; no arbitrary owner priority.
                ulong amount=m.Item==option.Item?produced:0UL;
                ulong before=m.Lots.Where(l=>l.Source==node&&l.Seller==owner)
                    .Aggregate(0UL,(sum,l)=>checked(sum+l.SupplyMicro));
                if(amount==before){goods.Add(baseline[i]);continue;}
                var next=m.Lots.Where(l=>l.Source!=node||l.Seller!=owner);
                if(amount>0UL)next=next.Append(new(owner,node,amount));
                var market=Market(m,next.OrderBy(l=>l.Source.FineStrategicCellId.Value)
                    .ThenBy(l=>l.Seller.Value).ToArray());
                if(market is null)break;
                goods.Add(market);
            }
            if(goods.Count!=markets.Count){unpriced.Add(option.Item);continue;}
            options.Add(new(option,goods.AsReadOnly()));
        }
        if(checks>bound||!ReferenceEquals(opening,session.Current)||!ReferenceEquals(prior,session.LatestAccepted))
            throw new InvalidOperationException("Specialization network budget or opening mismatch.");
        return new(session,opening,owner,new(null,Array.AsReadOnly(baseline)),options.ToArray(),
            unpriced.ToArray(),checked(local.QuoteCount+remoteQuotes),checks,bound,baselineProduction);
    }

    private sealed record PreparedMarket(CommodityId Item,SuefOwnerMarketDemand[] Rows,SuefOwnerMarketLot[] Lots,
        HashSet<PhysicalTacticalTileId> Destinations,
        IReadOnlyDictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),ulong> Rates,
        IReadOnlyDictionary<(CivilizationId Seller,PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),IReadOnlyList<SuefOwnerMarketTollRate>> Tolls,
        ulong CargoMultiple);
}
