using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

// Immutable detached inputs shared by all estimates in a single search.
// The caller cannot supply routes, observations, or a replacement census.
internal sealed class SuefTileMigrationInputs
{
    private readonly SuefConsecutiveEconomicSession _session;
    private readonly WorldState _opening;
    private readonly CivilizationId _owner;
    internal ILookup<PhysicalTacticalTileId,PhysicalWorkerRuntimeRecord> Residents {get;}
    internal IReadOnlySet<PhysicalTacticalTileId> Visible {get;}
    internal ILookup<PhysicalTacticalTileId,FoundationPhysicalPresenceDemand> Installed {get;}
    internal SuefMarketSignals? SelectionSignals {get;}
    internal SuefMarketSignals ReceiptSignals {get;}
    internal SuefTileOpportunityAccounting Accounting {get;}

    internal SuefTileMigrationInputs(SuefConsecutiveEconomicSession session,CivilizationId owner)
    {
        _session=session;_opening=session.Current;_owner=owner;
        var prior=session.LatestAccepted??throw new InvalidOperationException("Require accepted migration opening.");
        var provider=session.CurrentProvider;
        Residents=_opening.Workers.Workers.Where(w=>w.TacticalTileId.HasValue).ToLookup(w=>w.TacticalTileId!.Value);
        Visible=session.VisibilityFor(owner).UnitVisible.ToHashSet();
        Installed=(provider.InventoryDemand is { } inventory?
            SuefInstalledDemand.Project(_opening,provider,inventory).Demand:Array.Empty<FoundationPhysicalPresenceDemand>())
            .ToLookup(r=>r.Node);
        ReceiptSignals=SuefMarketSignals.From(prior.Witness.Demand,prior.Witness.Supply,prior.Witness.Lines);
        SelectionSignals=provider.MarketEventThresholdBasisPoints.HasValue?ReceiptSignals:null;
        Accounting=SuefTileOpportunityAccounting.From(prior,provider.SettleExperimentalMaintenance);
    }

    internal void RequireMatches(SuefConsecutiveEconomicSession session,CivilizationId owner)
    {
        if(!ReferenceEquals(session,_session)||!ReferenceEquals(_opening,session.Current)||owner!=_owner)
            throw new InvalidOperationException("Foreign or stale migration search inputs.");
    }
}

internal sealed record SuefTileMigrationScenario(
    IReadOnlyList<FoundationTemporalPhysicalProduction> Production,
    IReadOnlyList<SuefMigrationLocalMarket> Markets,BigInteger ReceiptProxyScaled);

/// <summary>Bounded two-endpoint stationary receipt proxy with actual
/// crossing time. Uses the same ordinary territorial selection and
/// aggregate output law as the native calendar. Not a market close,
/// nutrition forecast, path search, or permission to issue a move.</summary>
internal sealed class SuefTileMigrationEstimate
{
    private readonly SuefConsecutiveEconomicSession _session;
    private readonly WorldState _opening;
    internal SuefFounderStep Step {get;}
    internal ulong DelayMicro {get;}
    internal SuefTileMigrationScenario Stay {get;}
    internal SuefTileMigrationScenario Travel {get;}
    internal SuefTileMigrationScenario Arrive {get;}
    internal IReadOnlyList<SuefTileMaintenanceDelta> ArrivalMaintenanceChanges {get;}
    internal BigInteger? ArrivalMaintenanceDeltaScaled {get;}
    internal FoundationEconomicOpportunityScore? Score {get;}
    internal bool CashReserveSatisfied {get;}
    internal int QuoteCount {get;}
    internal int QuoteBound {get;}
    internal bool IsCurrent=>ReferenceEquals(_session.Current,_opening);
    internal bool Improving=>IsCurrent&&CashReserveSatisfied&&Score is { } score&&score.IncrementalMoneyNumerator.Sign>0;

    private SuefTileMigrationEstimate(SuefConsecutiveEconomicSession session,WorldState opening,SuefFounderStep step,
        ulong delay,SuefTileMigrationScenario stay,SuefTileMigrationScenario travel,SuefTileMigrationScenario arrive,
        FoundationEconomicOpportunityScore? score,bool cash,int quotes,int bound,
        SuefTileMaintenanceDelta[] maintenance,BigInteger? maintenanceDelta)
    {
        _session=session;_opening=opening;Step=step;DelayMicro=delay;Stay=stay;Travel=travel;Arrive=arrive;
        Score=score;CashReserveSatisfied=cash;QuoteCount=quotes;QuoteBound=bound;
        ArrivalMaintenanceChanges=Array.AsReadOnly(maintenance);ArrivalMaintenanceDeltaScaled=maintenanceDelta;
    }

    internal void RequireMatches(SuefConsecutiveEconomicSession session)
    {
        if(!ReferenceEquals(session,_session)||!IsCurrent)
            throw new InvalidOperationException("Foreign or stale tile migration evidence.");
    }

    internal static int TechnicalQuoteBound(FoundationActivityCommodityDemandPolicy demand)=>checked(6*(demand.Commodities.Count+1));

    internal static SuefTileMigrationEstimate Prepare(SuefConsecutiveEconomicSession session,Session physical,
        FoundationActivityCommodityDemandPolicy demand,SuefPhysicalCalendarPolicy time,SuefFounderStep step,
        ulong horizonMicro,BigInteger minimumCashScaled,int maxQuotes,SuefTileMigrationInputs? inputs=null)
    {
        if(horizonMicro==0UL||minimumCashScaled.Sign<0||maxQuotes<=0)
            throw new ArgumentException("Require positive horizon and quote budget and nonnegative reserve.");
        var opening=session.Current;var previous=session.LatestAccepted;
        var provider=session.CurrentProvider;
        if(!ReferenceEquals(physical.Current,opening)||previous is null||!ReferenceEquals(previous.State,opening)||
            provider.MilitaryUnits is not null||provider.Electrical is not null||provider.IndustrialWorkMoneyMicro.HasValue||
            opening.EdgeTravels.Pending.Count!=0||opening.Constructions.Projects.Any(p=>!p.IsActivated)||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated))
            throw new InvalidOperationException("Require accepted stationary primary opening.");
        var primary=provider.PrimaryProduction!;
        primary.Require(opening,demand);
        var worker=opening.Workers.Workers.SingleOrDefault(w=>w.Id==step.Worker);
        if(worker is null||worker.Owner!=step.Owner||worker.TacticalTileId!=step.Origin||
            worker.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other))
            throw new ArgumentException("Require own stationary migrant at actual origin.");
        // Authorize actual known crossing before inspecting destination.
        var crossing=physical.QuoteTimedStep(step,includeLegacyEffort:!time.PhysicalGroundEffort);
        ulong delay=time.DurationMicro(crossing,provider);
        int bound=TechnicalQuoteBound(demand);
        if(maxQuotes<bound)throw new InvalidOperationException("Tile migration quote budget exceeded.");
        inputs??=new SuefTileMigrationInputs(session,step.Owner);
        inputs.RequireMatches(session,step.Owner);
        if(!inputs.Visible.Contains(step.Target))
            throw new ArgumentException("Require current unit-visible destination.");
        var nodes=new[]{step.Origin,step.Target};
        var residents=inputs.Residents[step.Origin].Concat(inputs.Residents[step.Target]).ToArray();
        if(residents.Any(w=>w.Owner!=step.Owner||
            w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            throw new ArgumentException("Require own or empty stationary endpoints.");
        // No mineral forecast for a destination which cannot yet be
        // prospectively inspected. Do not price a restricted catalogue
        // and mistake its result for the actual full ordinary selection.
        if(primary.Minerals is not null&&!inputs.Residents[step.Target].Any(w=>w.Owner==step.Owner&&
            w.Activity is PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other))
            throw new ArgumentException("Mineral-profile estimate requires locally assessed destination.");
        var byNode=inputs.Installed;
        var signals=inputs.SelectionSignals;
        var receipts=inputs.ReceiptSignals;
        var other=residents.Where(w=>w.Id!=worker.Id).ToArray();
        int quotes=0;
        SuefTileMigrationScenario Scenario(PhysicalTacticalTileId residence,bool working)
        {
            // Preserve ID, owner, demand and prior H. Arrival adopts the
            // incumbent's activity; a new start has no incumbent authority.
            var moved=new PhysicalWorkerRuntimeRecord(worker.Id,worker.Owner,worker.CellId,worker.Commodity,
                worker.OutputMicroPerTurn,residence==step.Origin?worker.Activity:PhysicalWorkerActivity.Other,
                worker.DemandMultiplierMicro,residence,worker.Occupation,worker.NatalNode,worker.NatalCity,
                worker.BirthWaitTurns,worker.UniformCityDemography);
            var people=other.Append(moved).ToArray();
            var production=new List<FoundationTemporalPhysicalProduction>();
            var markets=new List<SuefMigrationLocalMarket>();
            BigInteger receipt=0;
            foreach(var node in nodes)
            {
                var local=people.Where(w=>w.TacticalTileId==node).ToArray();
                // During crossing, demand stays at origin but no migrant
                // production. Remaining labor may start a new activity.
                var labor=local.Where(w=>working||w.Id!=worker.Id).ToArray();
                var need=SuefTileOrdinaryAllocation.Need(demand,local,byNode[node]);
                FoundationTemporalPhysicalProduction[] output=Array.Empty<FoundationTemporalPhysicalProduction>();
                if(labor.Length>0)
                {
                    var incumbent=labor.Where(w=>w.Activity==PhysicalWorkerActivity.Producing)
                        .Select(w=>new FoundationTileSpecialization(node,w.Occupation!.Value,w.Commodity)).Distinct().SingleOrDefault();
                    var choice=SuefTileOrdinaryAllocation.Choose(opening,primary,node,
                        labor.Select(w=>new SuefTileAvailableLabor(w,1_000_000U)).ToArray(),need,
                        incumbent:incumbent,signals:signals);
                    quotes=checked(quotes+choice.Quotes);
                    if(choice.Selection is { } selected)
                    {
                        var assigned=labor.Select(w=>SuefTileOrdinaryAllocation.Assign(w,selected)).ToArray();
                        var timeline=assigned.Select(w=>new FoundationPersistentWorkerSlice(w.Id,node,0U,1_000_000U,
                            PhysicalWorkerActivity.Producing,selected.Occupation,null)).ToArray();
                        output=SuefTileProductivityProjection.Project(opening,primary,assigned.ToDictionary(w=>w.Id),timeline);
                        quotes=checked(quotes+1);
                        production.AddRange(output);
                    }
                }
                foreach(var item in demand.Commodities.OrderBy(i=>i.Value))
                {
                    ulong q=output.Where(r=>r.Commodity==item).Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro));
                    ulong d=need[item];
                    markets.Add(new(node,item,d,q,q));
                    receipt+=SuefTileOpportunityAccounting.Receipt(receipts,step.Owner,node,item,d,q);
                }
            }
            return new(production.AsReadOnly(),markets.AsReadOnly(),receipt);
        }
        var stay=Scenario(step.Origin,true);
        var travel=Scenario(step.Origin,false);
        var arrive=Scenario(step.Target,true);
        var lost=stay.ReceiptProxyScaled-travel.ReceiptProxyScaled;
        // The traveler retains demand at origin during the crossing.
        // After arrival, only the worker's demand moves; installed capital
        // (including dormant assets) and its demand stay in place.
        var ownNeed=SuefTileOrdinaryAllocation.Need(demand,new[]{worker},Array.Empty<FoundationPhysicalPresenceDemand>());
        var changes=ownNeed.Where(p=>p.Value>0UL).OrderBy(p=>p.Key.Value).SelectMany(p=>new[]{
            inputs.Accounting.Maintenance(step.Owner,step.Origin,p.Key,-(BigInteger)p.Value),
            inputs.Accounting.Maintenance(step.Owner,step.Target,p.Key,p.Value)}).ToArray();
        var maintenance=SuefTileOpportunityAccounting.Total(changes);
        var gain=arrive.ReceiptProxyScaled-stay.ReceiptProxyScaled;
        // Unobserved new buyer buckets remain unpriced. An unusual gain
        // during travel is left unscored under the existing comparator.
        var score=lost.Sign<0||!maintenance.HasValue?null:FoundationEconomicOpportunityComparison.Evaluate(new(
            FoundationEconomicOpportunityKind.Expansion,step.Target.FineStrategicCellId.Value,delay,
            BigInteger.Zero,lost,gain-maintenance.Value),horizonMicro);
        if(quotes>bound||!ReferenceEquals(opening,session.Current)||!ReferenceEquals(previous,session.LatestAccepted))
            throw new InvalidOperationException("Tile migration opening or quote bound changed.");
        return new(session,opening,step,delay,stay,travel,arrive,score,
            opening.Treasury.Get(step.Owner).CashScaled>=minimumCashScaled,quotes,bound,changes,maintenance);
    }
}
