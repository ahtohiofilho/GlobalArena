using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefRecomposedConstructionChoice(PhysicalWorkerId Worker,
    FoundationProductiveTarget? Target,PhysicalTacticalEdgeId? Edge,StrategicCellId? Bank,
    PhysicalTacticalTileId? Neighbor,bool Coastal,ulong? ProjectId,ulong RemainingWorkMicro);

internal sealed record SuefRecomposedConstructionIntent(SuefRecomposedConstructionChoice Site,ulong MoneyMicro);

internal sealed partial class SuefRecomposedFirstPublication
{
    internal IReadOnlyList<SuefRecomposedConstructionChoice> PlayerConstructionChoices(CivilizationId owner,PhysicalWorkerId worker)
    {
        var row=State.Workers.Workers.SingleOrDefault(w=>w.Owner==owner&&w.Id==worker);
        if(row?.TacticalTileId is not { } node||
            row.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)||
            State.EdgeTravels.Pending.Any(p=>p.Worker==worker)||_provider.ConstructionRate is null)
            return Array.Empty<SuefRecomposedConstructionChoice>();
        var result=new List<SuefRecomposedConstructionChoice>();
        var selection=Specialization.Read(node);
        if(selection is not null&&!State.Workers.Workers.Any(w=>w.TacticalTileId==node&&w.Owner!=owner))
        {
            var target=FoundationTerritorialProductionPolicy.Target(node,selection.Occupation,selection.Item);
            var projects=State.ProductiveInfrastructure.Projects.Where(p=>p.Target==target&&!p.IsActivated).ToArray();
            if(_provider.Primary.SupportsTarget(target))
            {
                foreach(var p in projects.Where(p=>p.Investor==owner&&!p.IsComplete))
                    result.Add(new(worker,target,null,null,null,false,p.Id,p.RequiredWorkMicro-p.CompletedWorkMicro));
                if(projects.Length==0&&State.ProductiveInfrastructure.Projects.All(p=>p.Target!=target||p.Investor==owner))
                    result.Add(new(worker,target,null,null,null,false,null,0));
            }
        }
        var topology=_provider.World.Topology;
        var land=node.FineStrategicCellId;
        if(_provider.World.SurfaceAt(land)!=FoundationFineSurfaceKind.Land)return result.AsReadOnly();
        foreach(var id in topology.Cells[checked((int)land.Value-1)].IncidentEdgeIds.OrderBy(e=>e.Value))
        {
            var edge=new PhysicalTacticalEdgeId(topology.Parameters,id);
            var other=topology.Edges[checked((int)id.Value-1)].IncidentCellIds.Single(c=>c!=land);
            var neighbor=new PhysicalTacticalTileId(topology.Parameters,other);
            if(!_accepted.Knowledge(owner).KnownTiles.Contains(neighbor))continue;
            if(_provider.Logistics.HasFinanceableEdge(edge)&&_accepted.IsKnownConstructionSite(owner,edge,node,null))
                Add(edge,null,neighbor,_provider.World.SurfaceAt(other)==FoundationFineSurfaceKind.OpenWater);
            if(_provider.Logistics.HasNavigableRiverBank(edge,land)&&_accepted.IsKnownConstructionSite(owner,edge,node,land))
                Add(edge,land,neighbor,false);
        }
        return result.AsReadOnly();

        void Add(PhysicalTacticalEdgeId edge,StrategicCellId? bank,PhysicalTacticalTileId neighbor,bool coastal)
        {
            var projects=State.Constructions.Projects.Where(p=>p.Edge==edge&&p.SuefRiverBank==bank).ToArray();
            foreach(var p in projects.Where(p=>p.Investor==owner&&!p.IsComplete&&!p.IsActivated))
                result.Add(new(worker,null,edge,bank,neighbor,coastal,p.Id,p.RequiredWorkMicro-p.CompletedWorkMicro));
            if(projects.All(p=>p.IsActivated&&p.Investor==owner))
                result.Add(new(worker,null,edge,bank,neighbor,coastal,null,0));
        }
    }

    // Authorization is a discarded fork. Project IDs are assigned by the
    // real ledger, not guessed by presentation. No economic close on draft.
    internal (SuefProductiveFundingOrder[] Productive,FoundationProductiveWorkerAssignment[] Work,
        SuefEdgeFundingOrder[] Edges,FoundationConstructionWorkerAssignment[] EdgeWork)
        PreparePlayerConstruction(CivilizationId owner,SuefRecomposedConstructionIntent intent)
    {
        ArgumentNullException.ThrowIfNull(intent);
        var site=intent.Site;
        if(!PlayerConstructionChoices(owner,site.Worker).Contains(site)||
            (site.ProjectId.HasValue?intent.MoneyMicro!=0UL:intent.MoneyMicro==0UL))
            throw new ArgumentException("Require current owned construction site and appropriate funding.");
        var fork=Fork();
        if(site.Target is { } target)
        {
            var funding=site.ProjectId.HasValue?Array.Empty<SuefProductiveFundingOrder>():
                new[]{new SuefProductiveFundingOrder(owner,target,intent.MoneyMicro)};
            foreach(var order in funding)_provider.ReserveProductive(fork,order);
            var id=site.ProjectId??fork.Current.ProductiveInfrastructure.Projects.Max(p=>p.Id);
            return (funding,new[]{new FoundationProductiveWorkerAssignment(site.Worker,id)},
                Array.Empty<SuefEdgeFundingOrder>(),Array.Empty<FoundationConstructionWorkerAssignment>());
        }
        var edges=site.ProjectId.HasValue?Array.Empty<SuefEdgeFundingOrder>():
            new[]{new SuefEdgeFundingOrder(owner,site.Edge!.Value,intent.MoneyMicro){RiverBank=site.Bank}};
        foreach(var order in edges)_provider.ReserveEdge(fork,order);
        var edgeId=site.ProjectId??fork.Current.Constructions.Projects.Max(p=>p.Id);
        return (Array.Empty<SuefProductiveFundingOrder>(),Array.Empty<FoundationProductiveWorkerAssignment>(),
            edges,new[]{new FoundationConstructionWorkerAssignment(site.Worker,edgeId)});
    }
}
