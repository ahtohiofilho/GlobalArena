using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefColonizationTurn(WorldStateHash Hash,SuefConnectedEconomyReading Economy,
    BigInteger CashScaled,PhysicalTacticalTileId? WorkerNode,bool JourneyPending);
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
            var worker=close.State.Workers.Workers.Single(w=>w.Id==step.Worker);
            rows.Add(new(close.Hash,economic,close.State.Treasury.Get(step.Owner).CashScaled,
                worker.TacticalTileId,close.State.EdgeTravels.Pending.Any(p=>p.Worker==step.Worker)));
        }
        return new(rows.AsReadOnly());
    }
}
