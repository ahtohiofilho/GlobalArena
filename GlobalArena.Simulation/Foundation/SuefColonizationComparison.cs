using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Owner-scoped detached comparison evidence; never persisted or fed back
// into market decisions. Read actual ending census, productive time and H.
internal sealed record SuefColonizationWorkerEvidence(PhysicalWorkerId Worker,CommodityId Item,
    PhysicalWorkerOccupation? Occupation,PhysicalTacticalTileId? Node,ulong ProductiveTimeMicro,
    BigInteger? ClosingEfficiencyMicro);

internal sealed record SuefColonizationTurn(WorldStateHash Hash,SuefConnectedEconomyReading Economy,
    BigInteger CashScaled,PhysicalTacticalTileId? WorkerNode,bool JourneyPending)
{
    internal IReadOnlyList<SuefColonizationWorkerEvidence> Workers { get; init; }=Array.Empty<SuefColonizationWorkerEvidence>();
    internal IReadOnlyList<PhysicalTacticalTileId> AffectedNodes { get; init; }=Array.Empty<PhysicalTacticalTileId>();

    internal static SuefColonizationTurn Capture(SuefFirstEconomicPublication close,SuefConnectedEconomyReading economy,
        SuefFounderStep step)
    {
        var state=close.State;
        var people=state.Workers.Workers.Where(w=>w.Owner==step.Owner).OrderBy(w=>w.Id.Value).ToArray();
        var timeline=close.Witness.Timeline.ToLookup(s=>s.Worker);
        var workers=people.Select(w=>new SuefColonizationWorkerEvidence(w.Id,w.Commodity,w.Occupation,w.TacticalTileId,
            timeline[w.Id].Where(s=>s.Activity==PhysicalWorkerActivity.Producing)
                .Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro)),
            state.HumanEfficiency is {AppliesToProduction:true} nutrition?
                nutrition.ReadProductionEfficiency(w,state.Treasury.LastSettledEconomicCycleOrdinal):null)).ToArray();
        var nodes=people.Where(w=>w.TacticalTileId.HasValue).Select(w=>w.TacticalTileId!.Value)
            .Append(step.Origin).Append(step.Target).ToHashSet();
        return new(close.Hash,economy,state.Treasury.Get(step.Owner).CashScaled,
            people.Single(w=>w.Id==step.Worker).TacticalTileId,state.EdgeTravels.Pending.Any(p=>p.Worker==step.Worker))
        { Workers=Array.AsReadOnly(workers),AffectedNodes=Array.AsReadOnly(close.Witness.LocalEventNodes
            .Where(nodes.Contains).OrderBy(n=>n.FineStrategicCellId.Value).ToArray()) };
    }
}
internal sealed record SuefColonizationScenario(IReadOnlyList<SuefColonizationTurn> Turns)
{
    internal BigInteger OperatingResultScaled=>Turns.Aggregate(BigInteger.Zero,
        (sum,t)=>sum+t.Economy.ObservedOperatingResultScaled!.Value);
    internal BigInteger ClosingCashScaled=>Turns[^1].CashScaled;
}
internal sealed record SuefColonizationComparison(SuefFounderStep Step,WorldStateHash OpeningHash,
    ulong CrossingDurationMicro,SuefColonizationScenario Stay,SuefColonizationScenario Expand)
{
    internal BigInteger IncrementalOperatingResultScaled=>Expand.OperatingResultScaled-Stay.OperatingResultScaled;
    internal BigInteger IncrementalClosingCashScaled=>Expand.ClosingCashScaled-Stay.ClosingCashScaled;
    internal bool Arrived=>Expand.Turns[^1].WorkerNode==Step.Target && !Expand.Turns[^1].JourneyPending;

    // Invoked only on private independent session branches. No artificial
    // terminal revenue, extrapolation, funding or demographic purchase.
    internal static SuefColonizationScenario Run(SuefConsecutiveEconomicSession branch,SuefFounderStep step,
        int turns,bool expand)
    {
        var rows=new List<SuefColonizationTurn>(turns);
        for(int i=0;i<turns;i++)
        {
            var close=branch.Advance(expand && i==0?new[]{step}:Array.Empty<SuefFounderStep>());
            var economic=SuefConnectedEconomy.Read(branch,step.Owner);
            if(economic is not {MaintenanceSettled:true,ObservedOperatingResultScaled:not null})
                throw new InvalidOperationException("Matched branch lacks realized maintenance evidence.");
            rows.Add(SuefColonizationTurn.Capture(close,economic,step));
        }
        return new(rows.AsReadOnly());
    }
}
