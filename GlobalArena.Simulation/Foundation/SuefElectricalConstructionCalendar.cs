using GlobalArena.Runtime;
using GlobalArena.World;
using Session=GlobalArena.Runtime.WorldState.SuefGenesisExploration;

namespace GlobalArena.Simulation.Foundation;

// A line and a generator have separate typed project identities.
internal sealed record SuefElectricalFundingOrder(CivilizationId Owner,PhysicalTacticalTileId? Node,
    PhysicalTacticalEdgeId? Edge,FoundationGeneratorFamily? Family,ulong MoneyMicro);
internal sealed record SuefElectricalWorkOrder(PhysicalWorkerId Worker,ulong? GeneratorId,PhysicalTacticalEdgeId? Edge);

internal static class SuefElectricalConstructionCalendar
{
    internal static FoundationElectricalInstallation Reserve(Session fork,SuefBoundNaturalLogistics provider,
        FoundationElectricalInstallation? prior,IReadOnlyList<SuefElectricalFundingOrder> orders)
    {
        var policy=provider.Electrical??throw new InvalidOperationException("Explicit electrical orders require the manual policy.");
        var geography=provider.Geography;
        return ReserveCore(fork,policy,geography.Surface.Source.World.PhysicalTopology,geography.Surface.SurfaceAt,
            ()=>geography.NaturalEnergy,prior,orders);
    }

    internal static FoundationElectricalInstallation ReserveRecomposed(Session fork,SuefRecomposedCalendarProvider provider,
        FoundationElectricalInstallation? prior,IReadOnlyList<SuefElectricalFundingOrder> orders)
    {
        var policy=provider.ElectricalConstruction??throw new InvalidOperationException("Recomposed electrical construction disabled.");
        var world=provider.World;
        if(fork.Current.WorldBinding!=provider.Binding)throw new InvalidOperationException("Foreign recomposed electrical geography.");
        return ReserveCore(fork,policy,world.Topology,world.SurfaceAt,()=>world.NaturalEnergy,prior,orders);
    }

    private static FoundationElectricalInstallation ReserveCore(Session fork,SuefElectricalPolicy policy,
        StrategicTopology topology,Func<StrategicCellId,FoundationFineSurfaceKind> surfaceAt,
        Func<SuefNaturalEnergyGeography> atlas,FoundationElectricalInstallation? prior,
        IReadOnlyList<SuefElectricalFundingOrder> orders)
    {
        if(!policy.ManualOrders||policy.Physical!=topology.Parameters)
            throw new InvalidOperationException("Explicit electrical orders require the bound manual policy.");
        var installation=SuefElectricalTurn.RebindOpening(prior??new FoundationElectricalInstallation(topology,fork.Current.Civilizations.Civilizations,policy.References),fork.Current.Treasury);
        if(!SuefElectricalTurn.CapitalProjects(installation,fork.Current.Treasury).SequenceEqual(fork.Current.Treasury.SuefElectricalProjects))
            throw new InvalidOperationException("Electrical opening does not match canonical projects.");
        foreach(var o in orders)
        {
            if(o is null || o.MoneyMicro==0UL || !fork.Current.Civilizations.Civilizations.Contains(o.Owner) ||
                (!o.Node.HasValue && !o.Edge.HasValue) || o.Node.HasValue!=o.Family.HasValue ||
                (o.Node.HasValue && o.Edge.HasValue && (!policy.NaturalGeneration || o.Family!=FoundationGeneratorFamily.Hydro)))
                throw new ArgumentException("Require one typed electrical funding target and positive money.");
            if(o.Node is { } node)
            {
                if(!fork.KnownLand(o.Owner).Land.Contains(node))
                    throw new InvalidOperationException("Generator funding requires known land.");
                if(policy.NaturalGeneration)
                {
                    if((o.Family==FoundationGeneratorFamily.Hydro)!=o.Edge.HasValue ||
                        (o.Edge is { } hydro && !fork.IsKnownConstructionSite(o.Owner,hydro,node)) ||
                        SuefNaturalGeneration.Factor(o.Family!.Value,node,o.Edge,atlas())<=0)
                        throw new InvalidOperationException("Require a viable natural site and a known river edge for hydro.");
                }
                installation=installation.FundGenerator(fork.Current.Treasury,o.Owner,node,o.Family!.Value,o.MoneyMicro,o.Edge).Installation;
            }
            else
            {
                var edge=o.Edge!.Value;
                if(!fork.IsKnownConstructionSite(o.Owner,edge) ||
                    !topology.Edges[checked((int)edge.FineStrategicEdgeId.Value-1)].IncidentCellIds.All(
                        n=>surfaceAt(n)==FoundationFineSurfaceKind.Land))
                    throw new InvalidOperationException("Line funding requires a known land crossing.");
                installation=installation.FundLine(fork.Current.Treasury,o.Owner,edge,o.MoneyMicro,policy.ManualLineReference!).Installation;
            }
            // The private calendar fork books each new capital reservation once.
            fork.ApplyVerifiedElectricalProjects(SuefElectricalTurn.CapitalProjects(installation,fork.Current.Treasury));
        }
        return installation;
    }

    internal static FoundationElectricalInstallation Work(Session fork,FoundationElectricalInstallation installation,
        IReadOnlyList<SuefElectricalWorkOrder> orders,Dictionary<PhysicalWorkerId,uint> cursor,
        List<FoundationPersistentWorkerSlice> timeline)
    {
        if(orders.Count==0)return installation;
        const uint whole=FoundationPhysicalPresenceDemographicProjector.WholeTurnMicro;
        var people=fork.Current.Workers.Workers.ToDictionary(w=>w.Id);
        var generators=installation.Fleet.Projects.ToDictionary(p=>p.Id);
        var lines=installation.LineProjects.ToDictionary(p=>p.Line.Edge);
        foreach(var o in orders)
        {
            if(o is null || o.GeneratorId.HasValue==o.Edge.HasValue || !people.TryGetValue(o.Worker,out var worker) ||
                worker.Activity is PhysicalWorkerActivity.Traveling or PhysicalWorkerActivity.Military ||
                cursor[o.Worker]>=whole || worker.TacticalTileId is not { } tile)
                throw new InvalidOperationException("Electrical work requires a typed target and available worker time.");
            if(o.GeneratorId is { } id)
            {
                if(!generators.TryGetValue(id,out var project) || project.IsActivated || project.Progress.IsComplete ||
                    worker.Owner!=project.Owner || tile!=project.Node)
                    throw new InvalidOperationException("Electrical work requires own pending generator at worker node.");
            }
            else if(!lines.TryGetValue(o.Edge!.Value,out var line) || line.Activated || line.Progress.IsComplete ||
                worker.Owner!=line.Line.Owner || !fork.IsKnownConstructionSite(worker.Owner,line.Line.Edge,tile))
                throw new InvalidOperationException("Electrical work requires own pending incident line.");
        }
        foreach(var group in orders.GroupBy(o=>(o.GeneratorId,o.Edge))
            .OrderBy(g=>g.Key.GeneratorId??ulong.MaxValue).ThenBy(g=>g.Key.Edge?.FineStrategicEdgeId.Value??0UL))
        {
            var team=group.Select(o=>o.Worker).OrderBy(id=>id.Value).ToArray();
            ulong? id=group.Key.GeneratorId;var edge=group.Key.Edge;
            var progress=id.HasValue?generators[id.Value].Progress:lines[edge!.Value].Progress;
            var (spent,total)=SuefTerrestrialConstructionCalendar.Allocate(team,cursor,progress);
            if(id.HasValue)
            {
                var p=generators[id.Value];
                installation=installation.WorkGenerator(p.Owner,p.Id,total).Installation;
                if(total==progress.RemainingEffortMicro)installation=installation.ActivateGenerator(p.Owner,p.Id);
            }
            else
            {
                var p=lines[edge!.Value];
                installation=installation.WorkLine(p.Line.Owner,p.Line.Edge,total).Installation;
                if(total==progress.RemainingEffortMicro)installation=installation.ActivateLine(p.Line.Owner,p.Line.Edge);
            }
            foreach(var worker in team)
            {
                if(spent[worker]==0UL)continue;
                uint duration=checked((uint)spent[worker]);
                timeline.Add(new(worker,people[worker].TacticalTileId!.Value,cursor[worker],duration,
                    PhysicalWorkerActivity.Other,PhysicalWorkerOccupation.Unassigned,null)
                    {ElectricalGeneratorId=id,ElectricalLineEdge=edge});
                cursor[worker]=checked(cursor[worker]+duration);
            }
        }
        fork.ApplyVerifiedElectricalProjects(SuefElectricalTurn.CapitalProjects(installation,fork.Current.Treasury));
        return installation;
    }
}
