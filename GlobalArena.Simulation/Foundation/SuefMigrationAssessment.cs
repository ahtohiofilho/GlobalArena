using System.Numerics;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

/// <summary>One authorized adjacent terrestrial opportunity, read-only.
/// Reuse the native expansion estimate and common opportunity comparator.
/// Both endpoints use the same own-source settled net unit receipts, so
/// this is conditional evidence, NOT a true destination marginal forecast.
/// Missing item coverage is explicit and never authorizes automatic travel.
/// Mineral evidence is restricted to current own stationary residence.
/// </summary>
internal sealed record SuefMigrationAssessment(SuefFounderStep Step,FoundationAiExpansionEstimate Estimate,
    FoundationEconomicOpportunityScore? Score,bool CashReserveSatisfied)
{
    internal bool CompleteItemEvidence=>Estimate.SourceUnknownItems==0 && Estimate.DestinationUnknownItems==0;

    // Match the current player projection's resident-local assessment.
    // Scout and commercial visibility alone never disclose geology.
    internal static bool HasLocalMineralEvidence(WorldState opening,CivilizationId owner,PhysicalTacticalTileId node)=>
        opening.Workers.Workers.Any(w=>w.Owner==owner && w.TacticalTileId==node &&
            w.Activity is PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other &&
            !opening.EdgeTravels.Pending.Any(p=>p.Worker==w.Id));

    internal static SuefMigrationAssessment Evaluate(Session physical,SuefFirstEconomicPublication? previous,
        SuefBoundNaturalLogistics provider,FoundationActivityCommodityDemandPolicy demand,
        SuefPhysicalCalendarPolicy time,SuefFounderStep step,ulong horizonMicro,BigInteger minimumCashScaled)
    {
        if(horizonMicro==0UL || minimumCashScaled.Sign<0)
            throw new ArgumentException("Explicit positive horizon and nonnegative cash reserve required.");
        var opening=physical.Current;
        if(previous is null || !ReferenceEquals(opening,previous.State))
            throw new InvalidOperationException("Migration evidence requires the latest accepted close.");
        if(provider.InventoryDemand is not null)
            throw new InvalidOperationException("Installed-demand migration forecast is not enabled yet.");
        var primary=provider.PrimaryProduction ?? throw new InvalidOperationException("Migration assessment needs bound primary production.");
        primary.Require(opening,demand);
        var worker=opening.Workers.Workers.SingleOrDefault(w=>w.Id==step.Worker);
        if(worker is null || worker.Owner!=step.Owner || worker.TacticalTileId!=step.Origin ||
            worker.Activity!=PhysicalWorkerActivity.Producing ||
            opening.EdgeTravels.Pending.Any(p=>p.Worker==step.Worker))
            throw new ArgumentException("Migration assessment requires an own stationary producer at its actual node.");
        // The existing scout authorization checks the known crossing BEFORE
        // the destination is inspected. Commercial sight is not a travel grant.
        var crossing=physical.QuoteTimedStep(step,includeLegacyEffort:!time.PhysicalGroundEffort);
        if(primary.Minerals is not null)
        {
            // Mirror automatic migration's no-foreign-resident scope before
            // any endpoint production forecast. Never price a hidden ore.
            if(opening.Workers.Workers.Any(w=>w.Owner!=step.Owner &&
                (w.TacticalTileId==step.Origin || w.TacticalTileId==step.Target)))
                throw new ArgumentException("Mineral-profile migration requires own or empty endpoints.");
            if(FoundationMineralCommodityCatalog.TryGetMineral(worker.Commodity,out _) &&
                !HasLocalMineralEvidence(opening,step.Owner,step.Target))
                throw new ArgumentException("Mineral destination requires current own stationary residence.");
        }
        ulong delay=time.DurationMicro(crossing,provider);
        var ownRows=previous.Witness.Lines.Where(l=>l.Seller==step.Owner && l.SourceTile==step.Origin)
            .GroupBy(l=>l.Commodity).OrderBy(g=>g.Key.Value)
            .Select(g=>new FoundationAiObservedItemIncome(g.Key,
                g.Aggregate(0UL,(sum,l)=>checked(sum+l.GoodsMicro)),
                g.Aggregate(BigInteger.Zero,(sum,l)=>sum+l.SellerNetScaled))).ToArray();
        var ownWorkers=opening.Workers.Workers.Where(w=>w.Owner==step.Owner).Select(w=>w.Id).ToHashSet();
        ulong productiveTime=previous.Witness.Timeline.Where(s=>ownWorkers.Contains(s.Worker) &&
            s.Node==step.Origin && s.Activity==PhysicalWorkerActivity.Producing)
            .Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro));
        var income=new FoundationAiRealizedIncomeEvidence(step.Owner,step.Origin,opening.Revision,previous.Hash,
            productiveTime,ownRows.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.NetSalesScaled),
            Array.AsReadOnly(ownRows));
        var choices=primary.Crops.Values.Select(c=>(Role:PhysicalWorkerOccupation.Agriculture,Item:c))
            .Append((Role:PhysicalWorkerOccupation.Forestry,Item:primary.Wood))
            .Append((Role:PhysicalWorkerOccupation.Mining,Item:primary.Stone)).ToArray();
        IReadOnlyDictionary<CommodityId,ulong> Outputs(PhysicalTacticalTileId node)
        {
            IEnumerable<(PhysicalWorkerOccupation Role,CommodityId Item)> options=choices;
            if(primary.Minerals is not null && HasLocalMineralEvidence(opening,step.Owner,node))
                options=options.Concat(FoundationMineralCommodityCatalog.Commodities
                    .Select(c=>(Role:PhysicalWorkerOccupation.Mining,Item:c)));
            return options.ToDictionary(c=>c.Item,c=>FoundationTemporalEconomicTurnProjector.ResolveProducedGoods(
                opening,worker,primary.QuoteWithCapital(opening,step.Owner,node,c.Role,c.Item).WholeTurnOutput,1_000_000UL));
        }
        // The actual movement cost is time only in the present land calendar.
        // No fictitious fare, road cost, or second monetary debit.
        var estimate=FoundationAiExpansionEstimate.Create(step.Target.FineStrategicCellId.Value,step.Worker,
            new(step.Origin,step.Target,0,0,delay),income,Outputs(step.Origin),Outputs(step.Target));
        var score=estimate.Quote is { } quote?FoundationEconomicOpportunityComparison.Evaluate(quote,horizonMicro):null;
        return new(step,estimate,score,opening.Treasury.Get(step.Owner).CashScaled>=minimumCashScaled);
    }
}
