using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Opt-in kernel host, not the legacy player/viewer or a persisted save.
// One accepted publication is the sole state authority. The human order
// batch can neither impersonate another owner nor supply AI policy.
internal sealed class SuefRecomposedCivilianHost
{
    private readonly SuefRecomposedCollectiveDiscoveryRequest _automation;
    internal CivilizationId Human {get;}
    internal SuefRecomposedFirstPublication Current {get;private set;}

    internal SuefRecomposedCivilianHost(SuefRecomposedFirstPublication opening,CivilizationId human,
        SuefRecomposedCollectiveDiscoveryRequest automation)
    {
        ArgumentNullException.ThrowIfNull(opening);
        ArgumentNullException.ThrowIfNull(automation);
        ArgumentNullException.ThrowIfNull(automation.Owners);
        var roster=automation.Owners.ToArray();
        if(!opening.State.Civilizations.Civilizations.Contains(human)||
            opening.State.WorldBinding?.IsRecomposedSuefWorld!=true||opening.State.Revision==0UL||
            opening.Maintenance is null||automation.MaxNativeCloses<=0||
            roster.Any(r=>r is null||r.Owner==human||
                !opening.State.Civilizations.Civilizations.Contains(r.Owner)||r.MaxNativeCloses!=automation.MaxNativeCloses||
                r.Turns<2||r.MinimumCashScaled.Sign<0||r.MarginScaled.Sign<0||!Enum.IsDefined(r.Objective))||
            roster.Select(r=>r.Owner).Distinct().Count()!=roster.Length)
            throw new ArgumentException("Require accepted recomposed civilian opening and distinct authorized nonhuman policies.");
        Human=human;Current=opening;
        _automation=new(Array.AsReadOnly(roster.OrderBy(r=>r.Owner.Value).ToArray()),automation.MaxNativeCloses);
    }

    // The expected opening binds a submission to the accepted turn;
    // rejected or stale orders cannot advance or modify host state.
    internal SuefRecomposedCollectiveDiscoveryReceipt Advance(WorldStateHash expectedOpening,
        IEnumerable<SuefFounderStep> commands,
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
        ArgumentNullException.ThrowIfNull(commands);
        var opening=Current;
        if(expectedOpening!=opening.Hash)throw new InvalidOperationException("Stale civilian opening.");
        var steps=commands.ToArray();
        var funding=productiveFunding?.ToArray()??Array.Empty<SuefProductiveFundingOrder>();
        var work=productiveConstruction?.ToArray()??Array.Empty<FoundationProductiveWorkerAssignment>();
        var roads=edgeFunding?.ToArray()??Array.Empty<SuefEdgeFundingOrder>();
        var roadWork=edgeConstruction?.ToArray()??Array.Empty<FoundationConstructionWorkerAssignment>();
        var growth=growthOrders?.ToArray()??Array.Empty<SuefGrowthPurchaseOrder>();
        var occupations=occupationOrders?.ToArray()??Array.Empty<SuefLocalOccupationOrder>();
        var energyFunding=electricalFunding?.ToArray()??Array.Empty<SuefElectricalFundingOrder>();
        var energyWork=electricalWork?.ToArray()??Array.Empty<SuefElectricalWorkOrder>();
        var factories=industrialFunding?.ToArray()??Array.Empty<SuefIndustrialFundingOrder>();
        var factoryWork=industrialWork?.ToArray()??Array.Empty<SuefIndustrialWorkOrder>();
        var own=opening.State.Workers.Workers.Where(w=>w.Owner==Human).Select(w=>w.Id).ToHashSet();
        if(steps.Any(s=>s.Owner!=Human||!own.Contains(s.Worker))||
            funding.Any(o=>o is null||o.Investor!=Human)||roads.Any(o=>o is null||o.Investor!=Human)||
            work.Any(o=>o is null||!own.Contains(o.Worker))||roadWork.Any(o=>o is null||!own.Contains(o.Worker))||
            growth.Any(o=>o is null||o.Owner!=Human)||
            occupations.Any(o=>o is null||o.Owner!=Human||!own.Contains(o.Worker))||
            energyFunding.Any(o=>o is null||o.Owner!=Human)||energyWork.Any(o=>o is null||!own.Contains(o.Worker))||
            factories.Any(o=>o is null||o.Owner!=Human)||factoryWork.Any(o=>o is null||!own.Contains(o.Worker)))
            throw new ArgumentException("Only human-owned orders and workers may enter this boundary.");
        // Native calendar independently checks project ownership, origin,
        // geography, reserve, work and collective conversion completeness.
        var result=opening.AdvanceWithCollectiveDiscovery(_automation,steps,funding,work,roads,roadWork,growth,occupations,energyFunding,energyWork,factories,factoryWork);
        if(!ReferenceEquals(Current,opening)||result.Publication.State.Revision!=checked(opening.State.Revision+1UL))
            throw new InvalidOperationException("Civilian host must accept exactly one next close.");
        Current=result.Publication;
        return result;
    }
}
