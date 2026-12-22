using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefRecomposedGrowthReceipt(SuefRecomposedFirstPublication Publication,
    SuefTerritorialAutomationStatus Status,SuefAiGrowthTrigger Triggers,SuefTileGrowthEstimate? Estimate,
    bool SubmittedPurchase);

internal sealed partial class SuefRecomposedFirstPublication
{
    // Branch-local scheduling metadata, not canonical state or a cached price.
    // A manual Advance returns a fresh unscheduled publication.
    private sealed record GrowthSchedule(SuefTileGrowthAutomationRequest Request,
        bool Refresh,SuefMarketSignals PriorSignals);
    private GrowthSchedule? _growthSchedule;

    internal SuefTileGrowthEstimate AssessTileGrowth(CivilizationId owner,ulong horizonMicro,
        BigInteger minimumCashScaled,int maxCohorts)
        =>SuefTileGrowthEstimate.PrepareRecomposed(this,_provider,_settlement.Demand,
            owner,horizonMicro,minimumCashScaled,maxCohorts);

    private SuefMarketSignals GrowthSignals()=>SuefMarketSignals.From(Close.Physical.Market.DemandByCivilization,
        Close.Physical.Market.SupplyLots,Close.Economic.Result.Accounting.Lines);

    private IEnumerable<PhysicalTacticalTileId> GrowthLocalEvents()
    {
        foreach(var reservation in GrowthReservations)
            foreach(var parent in reservation.Parents)yield return parent.Node;
        foreach(var motion in Close.Physical.MotionEvents)
            if(motion.Kind==SuefCalendarMotionKind.Arrive)
            {yield return motion.Step.Origin;yield return motion.Step.Target;}
        var opening=Close.Physical.Beginning;
        var previous=opening.SuefCapitalTracking?.Entries.ToDictionary(e=>e.Asset);
        var assets=new HashSet<SuefCapitalAssetKey>();
        foreach(var row in State.SuefCapitalTracking?.Entries??Array.Empty<SuefSurvivingCapitalLedger.Entry>())
            if(previous is null||!previous.TryGetValue(row.Asset,out var old)||
                old.CumulativeLossMoneyMicro!=row.CumulativeLossMoneyMicro)
                assets.Add(row.Asset);
        var oldProductive=opening.ProductiveInfrastructure.Projects.Where(p=>p.IsActivated).Select(p=>p.Id).ToHashSet();
        foreach(var p in State.ProductiveInfrastructure.Projects.Where(p=>p.IsActivated&&!oldProductive.Contains(p.Id)))
            assets.Add(new(p.Investor,p.Target,null,null));
        var oldEdges=opening.Constructions.Projects.Where(p=>p.IsActivated).Select(p=>p.Id).ToHashSet();
        foreach(var p in State.Constructions.Projects.Where(p=>p.IsActivated&&!oldEdges.Contains(p.Id)))
            assets.Add(new(p.Investor,null,p.Edge,p.SuefRiverBank));
        foreach(var asset in assets)
        {
            if(asset.Target is { } target)yield return target.Node;
            else if(asset.Edge is { } edge)
                foreach(var node in _provider.World.Topology.Edges[checked((int)edge.FineStrategicEdgeId.Value-1)].IncidentCellIds)
                    if(_provider.World.SurfaceAt(node)==FoundationFineSurfaceKind.Land)
                        yield return new PhysicalTacticalTileId(_provider.World.Topology.Parameters,node);
        }
    }

    internal SuefRecomposedGrowthReceipt AdvanceWithTileGrowthAutomation(SuefTileGrowthAutomationRequest request,
        IEnumerable<SuefFounderStep> commands,
        IReadOnlyList<SuefProductiveFundingOrder>? productiveFunding=null,
        IReadOnlyList<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IReadOnlyList<SuefEdgeFundingOrder>? edgeFunding=null,
        IReadOnlyList<FoundationConstructionWorkerAssignment>? edgeConstruction=null,
        IReadOnlyList<SuefGrowthPurchaseOrder>? growthOrders=null)
    {
        ArgumentNullException.ThrowIfNull(request);ArgumentNullException.ThrowIfNull(commands);
        if(!State.Civilizations.Civilizations.Contains(request.Owner)||request.HorizonMicro==0UL||
            request.MinimumCashScaled.Sign<0||request.MarginScaled.Sign<0||request.MaxCohorts<=0)
            throw new ArgumentException("Require owner, horizon, reserve, margin and cohort budget.");
        var steps=commands.ToArray();
        var normalized=request with {PlanningInputsChanged=false};
        SuefMarketSignals? signals=null;
        SuefRecomposedGrowthReceipt Publish(SuefTerritorialAutomationStatus status,bool refresh,
            SuefAiGrowthTrigger triggers=SuefAiGrowthTrigger.None,SuefTileGrowthEstimate? estimate=null,bool purchase=false)
        {
            if(purchase)
            {
                estimate!.RequireMatches(this);
                var purchasePrice=_provider.PurchasedGrowth!;
                var cash=State.Treasury.Get(request.Owner).CashScaled-request.MinimumCashScaled;
                var quote=purchasePrice.QuoteBatchWithinBudget(State.PurchasedDemography.Get(request.Owner),1UL,
                    BigInteger.Max(BigInteger.Zero,cash)/GlobalArenaMoneyScale.ExactScaledPerMoneyMicro);
                if(quote is null||quote.Value*GlobalArenaMoneyScale.ExactScaledPerMoneyMicro!=estimate.PurchaseCostScaled)
                    throw new InvalidOperationException("Growth admission no longer matches estimate.");
            }
            var next=Advance(steps,productiveFunding,productiveConstruction,edgeFunding,edgeConstruction,
                purchase?new[]{new SuefGrowthPurchaseOrder(request.Owner,1UL)}:growthOrders);
            if(request.Enabled)next._growthSchedule=new(normalized,refresh,signals??GrowthSignals());
            return new(next,status,triggers,estimate,purchase);
        }
        if(steps.Length!=0||productiveFunding is {Count:>0}||productiveConstruction is {Count:>0}||
            edgeFunding is {Count:>0}||edgeConstruction is {Count:>0}||growthOrders is {Count:>0})
            return Publish(SuefTerritorialAutomationStatus.ExplicitOrders,true);
        if(!request.Enabled)return Publish(SuefTerritorialAutomationStatus.DisabledScope,false);
        if(_provider.PurchasedGrowth is not { } price||!_provider.SettleMaintenance||
            Maintenance is null||!State.PurchasedDemography.IsInitialized||
            State.EdgeTravels.Pending.Count!=0||State.Constructions.Projects.Any(p=>!p.IsActivated)||
            State.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated)||
            State.Workers.Workers.Any(w=>!w.TacticalTileId.HasValue||w.Activity is not
                (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            return Publish(SuefTerritorialAutomationStatus.UnsupportedProfile,true);
        var previous=_growthSchedule;
        bool changed=request.PlanningInputsChanged||previous is null||previous.Refresh||previous.Request!=normalized;
        signals=GrowthSignals();
        uint threshold=_provider.MarketEventThresholdBasisPoints;
        var marketEvents=previous is not null&&threshold>0U?
            signals.ChangedNodes(previous.PriorSignals,threshold):Array.Empty<PhysicalTacticalTileId>();
        var events=SuefAiGrowthEventGate.DetectCore(State,State.Revision==1UL?null:Close.Physical.Beginning,
            request.Owner,price,request.MinimumCashScaled,changed,GrowthLocalEvents().Concat(marketEvents),
            nutritionThresholdBasisPoints:threshold);
        if(events==SuefAiGrowthTrigger.None)return Publish(SuefTerritorialAutomationStatus.QuietOpening,false);
        var estimate=AssessTileGrowth(request.Owner,request.HorizonMicro,request.MinimumCashScaled,request.MaxCohorts);
        var status=estimate.Evidence switch
        {
            SuefAiGrowthEvidence.NodeBudgetExceeded=>SuefTerritorialAutomationStatus.BudgetDeferred,
            SuefAiGrowthEvidence.NoEligibleParent=>SuefTerritorialAutomationStatus.NoCandidates,
            SuefAiGrowthEvidence.InsufficientCash=>SuefTerritorialAutomationStatus.QuietOpening,
            SuefAiGrowthEvidence.UnsupportedProfile=>SuefTerritorialAutomationStatus.UnsupportedProfile,
            _=>SuefTerritorialAutomationStatus.Planned
        };
        bool buy=SuefTileGrowthAutomation.Approves(estimate.Score,request.MarginScaled);
        return Publish(status,buy,events,estimate,buy);
    }
}
