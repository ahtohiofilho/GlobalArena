using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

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
    internal FoundationEconomicOpportunityScore? Score {get;}
    internal bool CashReserveSatisfied {get;}
    internal int QuoteCount {get;}
    internal int QuoteBound {get;}
    internal bool IsCurrent=>ReferenceEquals(_session.Current,_opening);
    internal bool Improving=>IsCurrent&&CashReserveSatisfied&&Score is { } score&&score.IncrementalMoneyNumerator.Sign>0;

    private SuefTileMigrationEstimate(SuefConsecutiveEconomicSession session,WorldState opening,SuefFounderStep step,
        ulong delay,SuefTileMigrationScenario stay,SuefTileMigrationScenario travel,SuefTileMigrationScenario arrive,
        FoundationEconomicOpportunityScore? score,bool cash,int quotes,int bound)
    {
        _session=session;_opening=opening;Step=step;DelayMicro=delay;Stay=stay;Travel=travel;Arrive=arrive;
        Score=score;CashReserveSatisfied=cash;QuoteCount=quotes;QuoteBound=bound;
    }

    internal void RequireMatches(SuefConsecutiveEconomicSession session)
    {
        if(!ReferenceEquals(session,_session)||!IsCurrent)
            throw new InvalidOperationException("Foreign or stale tile migration evidence.");
    }

    internal static SuefTileMigrationEstimate Prepare(SuefConsecutiveEconomicSession session,Session physical,
        FoundationActivityCommodityDemandPolicy demand,SuefPhysicalCalendarPolicy time,SuefFounderStep step,
        ulong horizonMicro,BigInteger minimumCashScaled,int maxQuotes)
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
        var visible=session.VisibilityFor(step.Owner).UnitVisible.ToHashSet();
        if(!visible.Contains(step.Target))
            throw new ArgumentException("Require current unit-visible destination.");
        var nodes=new[]{step.Origin,step.Target};
        var residents=opening.Workers.Workers.Where(w=>w.TacticalTileId is { } n&&nodes.Contains(n)).ToArray();
        if(residents.Any(w=>w.Owner!=step.Owner||
            w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            throw new ArgumentException("Require own or empty stationary endpoints.");
        // No mineral forecast for a destination which cannot yet be
        // prospectively inspected. Do not price a restricted catalogue
        // and mistake its result for the actual full ordinary selection.
        if(primary.Minerals is not null&&!SuefMigrationAssessment.HasLocalMineralEvidence(opening,step.Owner,step.Target))
            throw new ArgumentException("Mineral-profile estimate requires locally assessed destination.");
        int bound=checked(6*(demand.Commodities.Count+1));
        if(maxQuotes<bound)throw new InvalidOperationException("Tile migration quote budget exceeded.");
        var installed=provider.InventoryDemand is { } inventory?
            SuefInstalledDemand.Project(opening,provider,inventory).Demand.Where(r=>nodes.Contains(r.Node)).ToArray():
            Array.Empty<FoundationPhysicalPresenceDemand>();
        var byNode=installed.ToLookup(r=>r.Node);
        var signals=SuefTileOrdinaryAllocation.Signals(session);
        // Match ordinary choice on empty tiles. For receipt scoring reuse
        // accepted supplier-local market observations even when event
        // detection is disabled. Missing observations use the local proxy.
        var receipts=signals??SuefMarketSignals.From(previous.Witness.Demand,previous.Witness.Supply,previous.Witness.Lines);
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
                    receipt+=receipts.Adjust(step.Owner,node,item,
                        FoundationLocalBaseCalendarPlanner.LocalMarginalGross(d,0UL,0UL,q))*
                        FoundationPhysicalEconomicAccountingProposal.BasisPoints;
                }
            }
            return new(production.AsReadOnly(),markets.AsReadOnly(),receipt);
        }
        var stay=Scenario(step.Origin,true);
        var travel=Scenario(step.Origin,false);
        var arrive=Scenario(step.Target,true);
        var lost=stay.ReceiptProxyScaled-travel.ReceiptProxyScaled;
        var gain=arrive.ReceiptProxyScaled-stay.ReceiptProxyScaled;
        // The common comparator admits nonnegative forgone receipts.
        // An unusual gain during travel is left unscored, not clamped.
        var score=lost.Sign<0?null:FoundationEconomicOpportunityComparison.Evaluate(new(
            FoundationEconomicOpportunityKind.Expansion,step.Target.FineStrategicCellId.Value,delay,
            BigInteger.Zero,lost,gain),horizonMicro);
        if(quotes>bound||!ReferenceEquals(opening,session.Current)||!ReferenceEquals(previous,session.LatestAccepted))
            throw new InvalidOperationException("Tile migration opening or quote bound changed.");
        return new(session,opening,step,delay,stay,travel,arrive,score,
            opening.Treasury.Get(step.Owner).CashScaled>=minimumCashScaled,quotes,bound);
    }
}
