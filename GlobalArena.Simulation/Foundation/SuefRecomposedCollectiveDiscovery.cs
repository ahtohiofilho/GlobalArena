using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefRecomposedCollectiveDiscoveryRequest(
    IReadOnlyList<SuefRecomposedDiscoveryRequest> Owners,int MaxNativeCloses);

internal sealed record SuefRecomposedCollectiveDiscoveryReceipt(
    SuefRecomposedFirstPublication Publication,SuefTerritorialAutomationStatus Status,
    CivilizationId? AssessedOwner,SuefRecomposedDiscoveryReceipt? Review,
    IReadOnlyList<SuefCollectiveTileDiscoveryOwnerReading> Owners);

internal sealed partial class SuefRecomposedFirstPublication
{
    // Continuation belongs to the returned branch only. The dictionary
    // and pending set are copied before any update; forecasts and explicit
    // ordinary Advance calls do not inherit this coordinator.
    private sealed record CollectiveDiscoverySchedule(
        IReadOnlyDictionary<CivilizationId,DiscoverySchedule> Owners,
        IReadOnlySet<CivilizationId> PendingChanges,CivilizationId? PreviousOwner);
    private CollectiveDiscoverySchedule? _collectiveDiscovery;

    internal SuefRecomposedCollectiveDiscoveryReceipt AdvanceWithCollectiveDiscovery(
        SuefRecomposedCollectiveDiscoveryRequest request,IEnumerable<SuefFounderStep> commands,
        IReadOnlyList<SuefProductiveFundingOrder>? productiveFunding=null,
        IReadOnlyList<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IReadOnlyList<SuefEdgeFundingOrder>? edgeFunding=null,
        IReadOnlyList<FoundationConstructionWorkerAssignment>? edgeConstruction=null,
        IReadOnlyList<SuefGrowthPurchaseOrder>? growthOrders=null,
        IReadOnlyList<SuefLocalOccupationOrder>? occupationOrders=null,
        IReadOnlyList<SuefElectricalFundingOrder>? electricalFunding=null,
        IReadOnlyList<SuefElectricalWorkOrder>? electricalWork=null,
        IReadOnlyList<SuefIndustrialFundingOrder>? industrialFunding=null,
        IReadOnlyList<SuefIndustrialWorkOrder>? industrialWork=null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Owners);
        ArgumentNullException.ThrowIfNull(commands);
        var opening=State;
        var roster=request.Owners.ToArray();
        if(request.MaxNativeCloses<=0||roster.Any(r=>r is null)||
            roster.Select(r=>r.Owner).Distinct().Count()!=roster.Length)
            throw new ArgumentException("Require distinct authorized owners and shared positive budget.");
        foreach(var row in roster)
        {
            RequireDiscoveryRequest(opening,row);
            if(row.MaxNativeCloses!=request.MaxNativeCloses)
                throw new ArgumentException("Each owner must share the collective native-close budget.");
        }
        roster=roster.OrderBy(r=>r.Owner.Value).ToArray();
        var ids=roster.Select(r=>r.Owner).ToHashSet();
        var previous=_collectiveDiscovery;
        var schedules=previous?.Owners.Where(p=>ids.Contains(p.Key))
            .ToDictionary(p=>p.Key,p=>p.Value)??new Dictionary<CivilizationId,DiscoverySchedule>();
        var pending=previous?.PendingChanges.Where(ids.Contains).ToHashSet()??new HashSet<CivilizationId>();
        foreach(var row in roster)
            if(row.PlanningInputsChanged||(schedules.TryGetValue(row.Owner,out var saved)&&
                saved.Request!=(row with {PlanningInputsChanged=false})))
                pending.Add(row.Owner);

        var population=opening.Workers.Workers.Select(w=>w.Owner).ToHashSet();
        bool Enabled(SuefRecomposedDiscoveryRequest r)=>r.EnableConversion||r.EnableMigration||
            (r.EnableGrowth&&_provider.PurchasedGrowth is not null)||
            r.ProductiveInvestmentMoneyMicro>0UL||r.LogisticsInvestmentMoneyMicro>0UL;
        var eligible=roster.Where(r=>Enabled(r)&&population.Contains(r.Owner)).Select(r=>r.Owner).ToHashSet();
        var statuses=roster.ToDictionary(r=>r.Owner,r=>!Enabled(r)?SuefTerritorialAutomationStatus.DisabledScope:
            !eligible.Contains(r.Owner)?SuefTerritorialAutomationStatus.NoCandidates:SuefTerritorialAutomationStatus.AwaitingRotation);
        var last=previous?.PreviousOwner;
        SuefRecomposedCollectiveDiscoveryReceipt Finish(SuefRecomposedFirstPublication next,
            SuefTerritorialAutomationStatus status,CivilizationId? assessed=null,SuefRecomposedDiscoveryReceipt? review=null)
        {
            if(!ReferenceEquals(opening,State)||next.State.Revision!=checked(opening.Revision+1UL))
                throw new InvalidOperationException("Collective discovery must publish exactly one next close.");
            next._collectiveDiscovery=new(schedules,pending,last);
            return new(next,status,assessed,review,Array.AsReadOnly(roster.Select(r=>
                new SuefCollectiveTileDiscoveryOwnerReading(r.Owner,statuses[r.Owner])).ToArray()));
        }

        var steps=commands.ToArray();
        if(steps.Length!=0||productiveFunding is {Count:>0}||productiveConstruction is {Count:>0}||
            edgeFunding is {Count:>0}||edgeConstruction is {Count:>0}||growthOrders is {Count:>0}||
            occupationOrders is {Count:>0}||electricalFunding is {Count:>0}||electricalWork is {Count:>0}||industrialFunding is {Count:>0}||industrialWork is {Count:>0})
        {
            foreach(var owner in eligible)statuses[owner]=SuefTerritorialAutomationStatus.ExplicitOrders;
            return Finish(Advance(steps,productiveFunding,productiveConstruction,edgeFunding,edgeConstruction,
                growthOrders,occupationOrders,electricalFunding,electricalWork,industrialFunding,industrialWork),SuefTerritorialAutomationStatus.ExplicitOrders);
        }
        if(eligible.Count==0)
            return Finish(Advance(steps),statuses.Values.All(s=>s==SuefTerritorialAutomationStatus.DisabledScope)?
                SuefTerritorialAutomationStatus.DisabledScope:SuefTerritorialAutomationStatus.NoCandidates);
        var chosen=SuefTerritorialOwnerRotation.Order(eligible,last)[0];
        var selected=roster.Single(r=>r.Owner==chosen) with {PlanningInputsChanged=pending.Contains(chosen)};
        var result=AdvanceWithDiscoveredFinalistsCore(selected,schedules.GetValueOrDefault(chosen));
        statuses[chosen]=result.Status;
        // Busy global openings preserve both the owner's slot and its
        // preexisting tail. Defer pending policy resets until a real review.
        if(result.Status!=SuefTerritorialAutomationStatus.UnsupportedProfile)
        {
            schedules[chosen]=result.Publication._discoverySchedule!;
            pending.Remove(chosen);
            last=chosen;
        }
        return Finish(result.Publication,result.Status,chosen,result);
    }
}
