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
    private readonly SuefPreparedFaultWorld _world;
    internal FoundationInventoryDemandPolicy? InventoryDemand {get;}
    internal SuefCapitalLossPreviewPolicy? LossPolicy {get;}
    internal bool SettleMaintenance {get;}
    internal SuefRecomposedCalendarProvider(SuefPreparedFaultConsumers consumers,bool enableMaintenance=false)
    {
        _world=consumers.World;
        if(enableMaintenance)
        {
            InventoryDemand=consumers.InventoryDemand??throw new ArgumentException("Maintenance needs configured inventory demand.");
            LossPolicy=consumers.LossPolicy??throw new ArgumentException("Maintenance needs configured capital loss policy.");
            LossPolicy.RequireBasket(InventoryDemand);
            SettleMaintenance=consumers.SettleMaintenance;
        }
        _ground=consumers.CreateGroundCoast();
        _constructionRate=consumers.LogisticsPolicy.ConstructionMoneyMicroPerWholeWork;
        Primary=consumers.CreatePrimaryProduction();
        Logistics=consumers.CreateLogisticsOpening(_ground);
        if(Primary.Binding!=Binding||Logistics.Binding!=Binding)
            throw new InvalidOperationException("Recomposed production and travel bindings disagree.");
    }
    internal ulong GroundEffort(PhysicalTacticalEdgeId edge)=>_ground.GroundEffort(edge);
    internal SuefInstalledDemand.Reading? ReadInstalled(WorldState opening)
        =>InventoryDemand is { } inventory?SuefInstalledDemand.ProjectRecomposed(opening,_world,Primary,inventory):null;

    internal void ReserveProductive(WorldState.SuefGenesisExploration fork,SuefProductiveFundingOrder order)
        =>SuefBoundNaturalLogistics.ReserveBoundProductive(fork,order,Binding,Primary,_constructionRate);
}
