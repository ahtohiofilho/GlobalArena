using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Manual laboratory admission into the actual consecutive
/// session's verified close. No new authority over other workers or land;
/// the native calendar authorizes orders first. Existing native recipes
/// and legacy persistence remain untouched.</summary>
internal static class SuefTileSpecializationAdmission
{
    internal static FoundationTileSpecializationState Open(WorldState genesis,SuefBoundNaturalLogistics provider)
    {
        if(provider.PrimaryProduction is null||provider.AutomaticIdleAllocation||
            provider.AutomaticMigration is not null||
            provider.TerritorialProduction is {AllocateNewborns:true}||
            provider.TerritorialProduction?.AutomaticArrivalOwner is not null)
            throw new InvalidOperationException("Specialization admission currently requires manual primary assignment.");
        var parameters=provider.Geography.PhysicalIdentity.PhysicalParameters;
        var state=FoundationTileSpecializationState.FromFounders(parameters,genesis.Workers.Workers);
        RequireLand(state,provider.Geography);
        return state;
    }

    internal static FoundationTileSpecializationState Advance(FoundationTileSpecializationState prior,
        SuefTimedEconomicClose verified)
    {
        var orders=verified.Witness.OccupationOrders;
        var changes=new List<FoundationTileSpecializationChange>();
        if(verified.Witness.TileProductivity)
        {
            // Actual verified productive uses decide ordinary entry and
            // conflicting starts. Historic inactive selection is retained
            // until a real new productive use establishes another one.
            changes.AddRange(ActualChanges(prior,verified.Physical));
        }
        else foreach(var group in orders.GroupBy(o=>o.Node))
        {
            var first=group.First();
            if(group.Any(o=>o.Commodity!=first.Commodity||o.Occupation!=first.Occupation))
                throw new InvalidOperationException("Incompatible explicit productive orders on one tile.");
            var previous=prior.Read(first.Node);
            if(previous?.Item!=first.Commodity)
                changes.Add(new(first.Node,previous?.Item,first.Occupation,first.Commodity));
        }
        var next=prior.AdvanceCalendar(changes,verified.Physical.ProductionWorkers,verified.Physical.Timeline);
        RequireLand(next,verified.EffectiveProvider.Geography);
        // New productive funding must match an established selection.
        // Virgin tiles can be prepared without claiming a commodity.
        // Existing incompatible capital stays dormant; temporary work
        // and nonproductive infrastructure remain under native rules.
        foreach(var order in verified.Witness.ProductiveFunding)
            if(next.Read(order.Target.Node) is not null&&!next.UsesCapital(order.Target))
                throw new InvalidOperationException("New productive funding conflicts with tile specialization.");
        return next;
    }

    private static IEnumerable<FoundationTileSpecializationChange> ActualChanges(
        FoundationTileSpecializationState prior,SuefPhysicalCalendar physical)
    {
        var census=physical.ProductionWorkers.ToDictionary(w=>w.Id);
        foreach(var group in physical.Timeline.Where(s=>s.Activity==PhysicalWorkerActivity.Producing).GroupBy(s=>s.Node))
        {
            var selection=group.Select(s=>(Role:s.Occupation,Item:census[s.Worker].Commodity)).Distinct().Single();
            var previous=prior.Read(group.Key);
            if(previous?.Item!=selection.Item)
                yield return new(group.Key,previous?.Item,selection.Role,selection.Item);
        }
    }

    internal static FoundationTileSpecializationState AdvanceRecomposed(
        FoundationTileSpecializationState prior,SuefPhysicalCalendar physical)
    {
        if(physical.Beginning.WorldBinding?.IsRecomposedSuefWorld!=true||
            physical.Beginning.WorldBinding.SuefPhysicalParameters!=prior.Parameters)
            throw new ArgumentException("Foreign recomposed specialization.");
        // Actual productive slices have already been admitted against
        // the bound primary and land provider. Retain dormant selections.
        return prior.AdvanceCalendar(prior.MultipleTargets?Array.Empty<FoundationTileSpecializationChange>():ActualChanges(prior,physical),physical.ProductionWorkers,physical.Timeline);
    }

    private static void RequireLand(FoundationTileSpecializationState state,SuefPreparedWorldGeography geography)
    {
        if(state.Parameters!=geography.PhysicalIdentity.PhysicalParameters||
            state.Rows.Any(row=>geography.Surface.SurfaceAt(row.Node.FineStrategicCellId)!=FoundationFineSurfaceKind.Land))
            throw new InvalidOperationException("Tile specialization requires the bound native land surface.");
    }
}
