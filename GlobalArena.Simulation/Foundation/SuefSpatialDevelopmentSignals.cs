using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Local disclosed development alternatives. Native crossing clock and
// free freight resistance are distinct quantities; neither is a promise
// of actual route cost, sales, or the right to build on arrival.
internal static class SuefSpatialDevelopmentSignals
{
    internal sealed record Neighbor(SuefPrimaryProspect Natural,PhysicalTacticalEdgeId Edge,
        ulong CrossingTimeMicro,ulong EstimatedArrivalTurn,ulong FirstPossibleOperationTurn,
        ulong NaturalFreightMicroPerWholeCargo,ulong OwnCapitalFreightMicroPerWholeCargo,
        SuefWorkerContextChoice? RoadChoice,ulong? CompletedOwnRoadFreightMicroPerWholeCargo);
    internal sealed record Reading(WorldStateHash Opening,SuefPrimaryProspect Origin,
        bool ConsumptionContinues,bool CurrentProductionInterrupted,
        IReadOnlyList<Neighbor> Neighbors);

    internal static Reading? Read(SuefProvinceStationaryPublication opening,
        SuefRecomposedCalendarProvider provider,SuefPhysicalCalendarPolicy time,
        CivilizationId owner,PhysicalWorkerId worker)
    {
        var state=opening.State;
        if(!provider.ContinuousTerritorialExperiment||!opening.Specialization.MultipleTargets||
            state.WorldBinding!=provider.Binding||!time.PhysicalGroundEffort)
            throw new ArgumentException("Require bound experimental physical calendar.");
        var person=state.Workers.Workers.SingleOrDefault(w=>w.Owner==owner&&w.Id==worker);
        if(person?.TacticalTileId is not { } origin||
            person.Activity is not (PhysicalWorkerActivity.Other or PhysicalWorkerActivity.Producing)||
            state.EdgeTravels.Pending.Any(p=>p.Worker==worker))return null;
        var local=state.ProductiveInfrastructure.Projects.Where(p=>p.Target.Node==origin).ToArray();
        if(local.Any(p=>p.Investor!=owner))return null;
        bool capitalized=local.Where(p=>p.IsActivated).Select(p=>p.Target).Distinct()
            .Any(t=>SuefCapitalRead.Productive(state,state.ProductiveInfrastructure.Read(t))>0);
        ulong whole=FoundationPhysicalPresenceDemographicProjector.WholeTurnMicro;
        ulong available=provider.WildTravelCollection&&!capitalized?whole/2:whole;
        // Native disclosed prospects already intersect move choices and
        // known geography. Never quote undisclosed destinations.
        var prospects=opening.ReadPrimaryProspects(owner,worker);
        var here=prospects.Single(p=>p.Tile==origin);
        var roads=opening.WorkerContextChoices(owner,worker)
            .Where(c=>c.Action is SuefWorkerContextAction.BuildRoad or SuefWorkerContextAction.ContinueRoad)
            .ToLookup(c=>c.RoadEdge);
        var projects=state.Constructions.Projects.Where(p=>p.Investor==owner&&!p.SuefRiverBank.HasValue)
            .ToLookup(p=>p.Edge);
        var rows=new List<Neighbor>();
        foreach(var site in prospects.Where(p=>p.Tile!=origin))
        {
            // Quote against the accepted scout without a calendar fork.
            var edge=opening.QuoteSpatialStep(new(owner,worker,origin,site.Tile));
            var duration=time.DurationPhysicalMicro(provider.GroundEffort(edge));
            ulong arrival=duration/available+(duration%available==0?0UL:1UL);
            var stock=provider.NaturalGroundStock(edge);
            ulong commissioned=projects[edge].Where(p=>p.IsActivated)
                .Aggregate(0UL,(sum,p)=>checked(sum+p.FundedMoneyMicro));
            ulong surviving=commissioned==0?0:SuefCapitalRead.Surviving(state,
                new(owner,null,edge,null),commissioned);
            var road=roads[edge].SingleOrDefault();
            // Unloaded reference rates, with own known capital only.
            // Do not inspect foreign stock, infer rights, or subtract
            // these rates again from native settled net income.
            var ownRate=FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(stock,surviving);
            ulong? improved=road?.Action==SuefWorkerContextAction.BuildRoad?
                FoundationPhysicalAuthoritativeTransportProjector.ProjectUnitFreightCost(stock,checked(surviving+road.MoneyMicro)):null;
            rows.Add(new(site,edge,duration,arrival,checked(arrival+1),stock.FreePhysicalCostMicroPerWholeCargoUnit,
                ownRate,road,improved));
        }
        return new(opening.Hash,here,true,person.Activity==PhysicalWorkerActivity.Producing,rows.AsReadOnly());
    }
}
