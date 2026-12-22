using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// The two immutable natural providers are prepared once for this
// calendar proposal family. No per-worker or per-turn world generation.
internal sealed class SuefRecomposedCalendarProvider
{
    private readonly SuefRecomposedGroundCoastProvider _ground;
    internal SuefPrimaryProduction Primary {get;}
    internal SuefRecomposedLogisticsOpeningProvider Logistics {get;}
    internal RuntimeWorldBinding Binding=>_ground.Binding;
    private readonly ulong? _constructionRate;
    internal SuefRecomposedCalendarProvider(SuefPreparedFaultConsumers consumers)
    {
        _ground=consumers.CreateGroundCoast();
        _constructionRate=consumers.LogisticsPolicy.ConstructionMoneyMicroPerWholeWork;
        Primary=consumers.CreatePrimaryProduction();
        Logistics=consumers.CreateLogisticsOpening(_ground);
        if(Primary.Binding!=Binding||Logistics.Binding!=Binding)
            throw new InvalidOperationException("Recomposed production and travel bindings disagree.");
    }
    internal ulong GroundEffort(PhysicalTacticalEdgeId edge)=>_ground.GroundEffort(edge);

    internal void ReserveProductive(WorldState.SuefGenesisExploration fork,SuefProductiveFundingOrder order)
        =>SuefBoundNaturalLogistics.ReserveBoundProductive(fork,order,Binding,Primary,_constructionRate);
}
